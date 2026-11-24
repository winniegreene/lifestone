namespace Lifestone.Client.RetailUi.Input;

/// <summary>
/// Where the client keeps its key map files (retail's <c>*.keymap</c> files in the key map directory, the directory of the user-preferences file: <c>gmClient::InitKeymap</c>, 11.6096
/// 0x00402FE0); docs/retail-ui.md section 21.8.2. The name of the one to load at start is the client preference <c>Input.KeymapFile</c> (<see cref="RetailKeyMapSession.Preferences"/>).
/// The Godot host keeps the files under the user data; tests and automated runs use <see cref="MemoryKeymapStore"/>.
/// </summary>
public interface IRetailKeymapStore
{
    /// <summary>The key map files (names ending in <c>.keymap</c>, without a directory), in the store's order.</summary>
    IReadOnlyList<string> List();

    /// <summary>The text of <paramref name="name"/>, or null when there is none.</summary>
    string? Read(string name);

    /// <summary>Writes (replaces) <paramref name="name"/> with <paramref name="text"/>; a write the store refuses (read-only, a bad name, a disk error) throws <see cref="InvalidOperationException"/>.</summary>
    void Write(string name, string text);

    /// <summary>True when <paramref name="name"/> exists.</summary>
    bool Exists(string name);

    /// <summary>True when <paramref name="name"/> exists and cannot be written.</summary>
    bool IsReadOnly(string name);
}

/// <summary>A key map store in memory (the tests', and automated runs': nothing reaches the disk).</summary>
public sealed class MemoryKeymapStore : IRetailKeymapStore
{
    private readonly List<string> _order = [];
    private readonly Dictionary<string, string> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _readOnly = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How many times <see cref="Write"/> ran.</summary>
    public int WriteCount { get; private set; }

    /// <summary>Marks <paramref name="name"/> read-only (a test's way to make retail's can't-overwrite case).</summary>
    public void SetReadOnly(string name, bool readOnly)
    {
        if (readOnly)
        {
            _readOnly.Add(name);
        }
        else
        {
            _readOnly.Remove(name);
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> List() => [.. _order.Where(static n => n.EndsWith(".keymap", StringComparison.OrdinalIgnoreCase))];

    /// <inheritdoc/>
    public string? Read(string name) => _files.TryGetValue(name, out var text) ? text : null;

    /// <inheritdoc/>
    public void Write(string name, string text)
    {
        if (_readOnly.Contains(name))
        {
            throw new InvalidOperationException($"{name} is read-only");
        }

        if (!_files.ContainsKey(name))
        {
            _order.Add(name);
        }

        _files[name] = text;
        WriteCount++;
    }

    /// <inheritdoc/>
    public bool Exists(string name) => _files.ContainsKey(name);

    /// <inheritdoc/>
    public bool IsReadOnly(string name) => _files.ContainsKey(name) && _readOnly.Contains(name);
}
