using Lifestone.Client.RetailUi.Chat;

namespace Lifestone.Game.RetailUi;

/// <summary>
/// The chat's files on the Godot user data (<see cref="IChatFileStore"/>; docs/retail-ui.md section 21.2): <c>user://chatlogs/NAME</c>, the folder <c>/log</c> writes and <c>/loadfile</c> reads. A run with
/// isolated user data keeps its own. Only a bare file name is taken (<see cref="ChatFiles.IsBareName"/>); any other is an <see cref="IOException"/>, so nothing outside the folder is ever opened.
/// The copy's file stays open from its first append to its close, as retail's <c>s_pLogFile</c>, so a line costs one write and a flush on the game thread, not an open and a close.
/// </summary>
public sealed class GodotChatFileStore : IChatFileStore
{
    private const string Folder = "user://" + ChatFiles.Folder;

    private string? _openName;
    private Godot.FileAccess? _open;

    /// <inheritdoc/>
    public void Append(string name, string text)
    {
        var file = OpenForAppend(name);
        file.StoreString(text);
        file.Flush(); // each line reaches the file at once, so /loadfile and a crash both see every line copied
    }

    /// <inheritdoc/>
    public void Close(string name)
    {
        if (_open is not null && string.Equals(_openName, name, StringComparison.OrdinalIgnoreCase))
        {
            CloseOpen();
        }
    }

    /// <inheritdoc/>
    public string? Read(string name)
    {
        var path = PathOf(name);
        if (!Godot.FileAccess.FileExists(path))
        {
            return null;
        }

        using var file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read) ?? throw new IOException($"{path} could not be opened: {Godot.FileAccess.GetOpenError()}");
        return file.GetAsText();
    }

    /// <inheritdoc/>
    public long SizeOf(string name)
    {
        var path = PathOf(name);
        if (!Godot.FileAccess.FileExists(path))
        {
            return -1;
        }

        using var file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read) ?? throw new IOException($"{path} could not be opened: {Godot.FileAccess.GetOpenError()}");
        return (long)file.GetLength();
    }

    // The open file of the copy, or the file opened at its end (made with its folder when missing); another file open before is closed first.
    private Godot.FileAccess OpenForAppend(string name)
    {
        var path = PathOf(name);
        if (_open is not null && string.Equals(_openName, name, StringComparison.OrdinalIgnoreCase))
        {
            return _open;
        }

        CloseOpen();
        var made = Godot.DirAccess.MakeDirRecursiveAbsolute(Folder);
        if (made != Godot.Error.Ok)
        {
            throw new IOException($"{Folder} could not be made: {made}");
        }

        var exists = Godot.FileAccess.FileExists(path);
        var file = Godot.FileAccess.Open(path, exists ? Godot.FileAccess.ModeFlags.ReadWrite : Godot.FileAccess.ModeFlags.Write)
            ?? throw new IOException($"{path} could not be opened: {Godot.FileAccess.GetOpenError()}");
        file.SeekEnd();
        _open = file;
        _openName = name;
        return file;
    }

    private void CloseOpen()
    {
        if (_open is { } file)
        {
            _open = null;
            _openName = null;
            file.Close();
            file.Dispose();
        }
    }

    private static string PathOf(string name)
    {
        ChatFiles.RequireBareName(name);
        return Folder + "/" + name;
    }
}
