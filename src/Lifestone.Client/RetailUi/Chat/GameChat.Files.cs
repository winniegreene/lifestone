using Lifestone.Client.Diagnostics;

namespace Lifestone.Client.RetailUi.Chat;

// The chat's copy to a file (/log) and its command files (/loadfile) over the process's ChatFiles (docs/retail-ui.md section 21.2).
public sealed partial class GameChat
{
    /// <summary>The most characters <c>AddTextToScroll</c> writes to the copy and still shows (11.6096 0x005649F0: a <c>fprintf</c> that wrote more than 2,048 replaces the line on screen).</summary>
    public const int LongCopiedLine = 2048;

    private int _loadDepth;
    private Func<bool>? _closer;

    /// <summary>The process's chat files (the host's), or null in a rig without them.</summary>
    private ChatFiles? Files => _context.Manager.Services.ChatFiles;

    // AddTextToScroll (11.6096 0x005649F0): while the copy is open, a line that is not type 26 is written to it as its time stamp and text and a line end, after the language filter. A write of more
    // than LongCopiedLine characters stays in the file alone and the screen shows retail's line about it in the same type (which is written to the copy too) with no override destination, so each
    // window's mask decides where it shows. True when the line was replaced.
    private bool CopyTooLong(int type, string? prefix, string text)
    {
        if (Files is not { CopyName: not null } files)
        {
            return false;
        }

        var line = (prefix ?? string.Empty) + text;
        files.Copy(line);
        var written = line.Length + 1;
        if (written <= LongCopiedLine)
        {
            return false;
        }

        DeliverAt(type, "Wrote long string (" + written + " characters) to log file instead of to the screen.", 0, 0, null);
        return true;
    }

    // CloseLogFile (11.6096 0x0057BA90): "Chat log NAME closed." in type 0 while the copy is still open (so the copy's last line says it), then the close.
    private bool CloseCopy()
    {
        if (Files is not { CopyName: { } name } files)
        {
            return false;
        }

        Show(0, ChatFiles.ClosedLine(name));
        return files.CloseCopy();
    }

    // The process's files close an open copy through this chat while it is the world's (ChatFiles.Shutdown), so the closing line is shown and copied with its time stamp.
    private void AttachFiles()
    {
        if (Files is { } files)
        {
            _closer = CloseCopy;
            files.ChatCloser = _closer;
        }
    }

    // The copy stays open across world entries: leaving the world only stops this chat from closing it.
    private void DetachFiles()
    {
        if (Files is { } files && _closer is not null && ReferenceEquals(files.ChatCloser, _closer))
        {
            files.ChatCloser = null;
        }
    }

    private bool StartCopy(string name)
    {
        CloseCopy(); // StartCopyOutputToFile closes the open copy first
        if (Files is not { } files)
        {
            _context.Manager.LogOnce("chat:files", LogSeverity.Warning, "TODO(s05-chat-files): the host gave the chat no file store; /log and /loadfile cannot open a file");
            return false;
        }

        return files.StartCopy(name);
    }

    // LoadFile (11.6096 0x00582590): each piece the file gives (ChatCommands.LoadFileLines) is shown in type 0, then taken as a line typed in the window (OnChatCommand), so a plain line is said aloud by
    // the talk focus. A file that loads files runs inside this one, at most ChatCommands.MaxLoadFileDepth deep.
    private ChatFileLoad LoadFile(string name, uint windowId)
    {
        if (Files is not { } files)
        {
            _context.Manager.LogOnce("chat:files", LogSeverity.Warning, "TODO(s05-chat-files): the host gave the chat no file store; /log and /loadfile cannot open a file");
            return ChatFileLoad.NotOpened;
        }

        if (_loadDepth >= ChatCommands.MaxLoadFileDepth)
        {
            _context.Manager.Services.Log.Warn("chat", $"/loadfile: {name} was not run: it would be the {_loadDepth + 1}th file deep (Lifestone runs {ChatCommands.MaxLoadFileDepth})");
            return ChatFileLoad.TooDeep;
        }

        var text = files.Read(name, out var tooLarge);
        if (text is null)
        {
            return tooLarge ? ChatFileLoad.TooLarge : ChatFileLoad.NotOpened;
        }

        _loadDepth++;
        var lines = 0;
        try
        {
            foreach (var line in ChatCommands.LoadFileLines(text, LocalNow()))
            {
                Show(0, line);
                Submit(line, windowId);
                lines++;
            }
        }
        finally
        {
            _loadDepth--;
        }

        _context.Manager.Services.Log.Info("chat", $"/loadfile: {ChatFiles.Folder}/{name} ran {lines} line(s)");
        return ChatFileLoad.Loaded;
    }

    private sealed class FileCommands(GameChat owner) : IChatFileCommands
    {
        public bool StartCopy(string name) => owner.StartCopy(name);

        public bool CloseCopy() => owner.CloseCopy();

        public ChatFileLoad LoadFile(string name, uint windowId) => owner.LoadFile(name, windowId);
    }
}
