using Lifestone.Client.RetailUi.Input;

namespace Lifestone.Game.RetailUi;

/// <summary>
/// The key map files on the Godot user data (docs/retail-ui.md section 21.8.2; <see cref="IRetailKeymapStore"/>): <c>user://*.keymap</c>, retail's key map directory beside its
/// preferences (<c>gmClient::InitKeymap</c>, 11.6096 0x00402FE0). They live under <c>user://</c>, so a run with isolated user data keeps its own. A name with a path separator is refused.
/// </summary>
public sealed class GodotKeymapStore : IRetailKeymapStore
{
    private const string Folder = "user://";

    /// <inheritdoc/>
    public IReadOnlyList<string> List()
    {
        using var dir = Godot.DirAccess.Open(Folder);
        return dir is null ? [] : [.. dir.GetFiles().Where(static f => f.EndsWith(".keymap", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <inheritdoc/>
    public string? Read(string name)
    {
        var path = PathOf(name);
        if (!Godot.FileAccess.FileExists(path))
        {
            return null;
        }

        using var file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read) ?? throw new InvalidOperationException($"{path} could not be opened: {Godot.FileAccess.GetOpenError()}");
        return file.GetAsText();
    }

    /// <inheritdoc/>
    public void Write(string name, string text)
    {
        var path = PathOf(name);
        if (IsReadOnly(name))
        {
            throw new InvalidOperationException($"{path} is read-only");
        }

        using var file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Write) ?? throw new InvalidOperationException($"{path} could not be written: {Godot.FileAccess.GetOpenError()}");
        file.StoreString(text);
    }

    /// <inheritdoc/>
    public bool Exists(string name) => IsPlainName(name) && Godot.FileAccess.FileExists(Folder + name);

    /// <inheritdoc/>
    public bool IsReadOnly(string name)
    {
        if (!Exists(name))
        {
            return false;
        }

        var global = Godot.ProjectSettings.GlobalizePath(Folder + name);
        try
        {
            return File.Exists(global) && (File.GetAttributes(global) & FileAttributes.ReadOnly) != 0;
        }
        catch (IOException ex)
        {
            throw new InvalidOperationException($"{global} could not be inspected: {ex.Message}", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new InvalidOperationException($"{global} could not be inspected: {ex.Message}", ex);
        }
    }

    private static bool IsPlainName(string name) =>
        name.Length > 0 && !name.Contains('/', StringComparison.Ordinal) && !name.Contains((char)92, StringComparison.Ordinal) && !name.Contains(':', StringComparison.Ordinal);

    private static string PathOf(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (!IsPlainName(name))
        {
            throw new InvalidOperationException($"the key map file name {name} holds a path separator");
        }

        return Folder + name;
    }
}
